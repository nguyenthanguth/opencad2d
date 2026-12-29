using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What the review of M10 found in the tables, the layouts and the viewports.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class TableReviewTests : Drawings
    {
        private static T Get<T>(Transaction tr, ObjectId id, OpenMode mode = OpenMode.ForWrite)
            where T : DBObject => (T)tr.GetObject(id, mode);

        private ObjectId Add(ObjectId table, SymbolTableRecord record)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId id = Get<SymbolTable>(tr, table).Add(record);
            tr.AddNewlyCreatedDBObject(record, true);
            tr.Commit();
            return id;
        }

        private string NameOf(ObjectId id)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return Get<SymbolTableRecord>(tr, id, OpenMode.ForRead).Name;
        }

        private List<(string Kind, ObjectId Table, ObjectId Id)> Records() =>
            new List<(string, ObjectId, ObjectId)>
            {
                ("layer", Db.LayerTableId, Add(Db.LayerTableId, new LayerTableRecord { Name = "Own" })),
                ("ltype", Db.LinetypeTableId, Add(Db.LinetypeTableId, new LinetypeTableRecord { Name = "Own" })),
                ("style", Db.TextStyleTableId, Add(Db.TextStyleTableId, new TextStyleTableRecord { Name = "Own" })),
                ("block", Db.BlockTableId, Add(Db.BlockTableId, new BlockTableRecord { Name = "Own" })),
                ("ucs", Db.UcsTableId, Add(Db.UcsTableId, new UcsTableRecord { Name = "Own" })),
                ("view", Db.ViewTableId, Add(Db.ViewTableId, new ViewTableRecord { Name = "Own" })),
            };

        [Fact]
        public void ARecordRenamedInATransaction_HasItsNameAgainAfterTheAbort()
        {
            var wrong = new List<string>();

            foreach ((string kind, ObjectId table, ObjectId id) in Records())
            {
                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    Get<SymbolTableRecord>(tr, id).Name = "Taken back";
                }

                using Transaction read = Db.TransactionManager.StartTransaction();
                var owner = Get<SymbolTable>(read, table, OpenMode.ForRead);

                if (NameOf(id) != "Own" || !owner.Has("Own") || owner.Has("Taken back") || owner["own"] != id)
                {
                    wrong.Add(kind + " is " + NameOf(id));
                }
            }

            Assert.Empty(wrong);
        }

        [Fact]
        public void ARecordRenamed_IsUndoneAndRedone()
        {
            var wrong = new List<string>();

            foreach ((string kind, _, ObjectId id) in Records())
            {
                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    Get<SymbolTableRecord>(tr, id).Name = "Other";
                    tr.Commit();
                }

                Document.Undo();

                if (NameOf(id) != "Own")
                {
                    wrong.Add(kind + " after U is " + NameOf(id));
                }

                Document.Redo();

                if (NameOf(id) != "Other")
                {
                    wrong.Add(kind + " after REDO is " + NameOf(id));
                }
            }

            Assert.Empty(wrong);
        }

        [Fact]
        public void ARecordGivenNoName_OrOneWithABar_IsInvalidInput_AsAutoCAD()
        {
            var wrong = new List<string>();

            foreach ((string kind, _, ObjectId id) in Records())
            {
                foreach (string name in new[] { "", null, " ", "a<b", "a|b" })
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();

                    try
                    {
                        Get<SymbolTableRecord>(tr, id).Name = name;
                        wrong.Add(kind + " takes [" + name + "]");
                    }
                    catch (Exception e)
                    {
                        if (e.ErrorStatus != ErrorStatus.InvalidInput)
                        {
                            wrong.Add(kind + " [" + (name ?? "null") + "] " + e.ErrorStatus);
                        }
                    }
                }
            }

            Assert.Empty(wrong);

            // A block in no drawing takes no name at all, as AutoCAD 2021's.
            Assert.Equal(string.Empty, new BlockTableRecord { Name = "" }.Name);
        }

        private string Tabs(LayoutManager layouts)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var all = new List<(int Tab, string Name)>();

            foreach (DBDictionaryEntry entry in Get<DBDictionary>(tr, Db.LayoutDictionaryId, OpenMode.ForRead))
            {
                var layout = Get<Layout>(tr, entry.Value, OpenMode.ForRead);
                all.Add((layout.TabOrder, layout.LayoutName));
            }

            all.Sort();
            return string.Join(" ", all.Select(l => l.Name)) + " | " + layouts.CurrentLayout;
        }

        // AutoCAD 2021, m10/review1 q3: each in a transaction of its own that is aborted, while a command runs.
        [Fact]
        public void WhatIsDoneToLayoutsInAnAbortedTransaction_IsTakenBack_WhileACommandRuns() => Command(Aborted);

        private void Aborted()
        {
            HostApplicationServices.WorkingDatabase = Db;
            LayoutManager layouts = LayoutManager.Current;
            layouts.CreateLayout("K");
            var wrong = new List<string>();

            void Aborts(string what, string current, Action act)
            {
                string before = Tabs(layouts);

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    act();

                    if (layouts.CurrentLayout != current)
                    {
                        wrong.Add(what + " inside is " + layouts.CurrentLayout);
                    }
                }

                if (Tabs(layouts) != before)
                {
                    wrong.Add(what + " leaves " + Tabs(layouts) + " of " + before);
                }
            }

            Aborts("create", "Model", () => layouts.CreateLayout("G"));
            Aborts("rename", "Model", () => layouts.RenameLayout("K", "K2"));
            Aborts("delete", "Model", () => layouts.DeleteLayout("K"));
            Aborts("show", "K", () => layouts.CurrentLayout = "K");
            layouts.CurrentLayout = "K";
            Aborts("show another", "Layout1", () => layouts.CurrentLayout = "Layout1");
            Aborts("delete the current", "Layout1", () => layouts.DeleteLayout("K"));
            Aborts("rename the current", "K3", () => layouts.RenameLayout("K", "K3"));
            Assert.Empty(wrong);
            layouts.CurrentLayout = "K";
            ObjectId gone = layouts.GetLayoutId("K");
            layouts.DeleteLayout("K");
            Assert.Equal("Model Layout1 | Layout1", Tabs(layouts));
            Assert.True(gone.IsErased);
        }

        // AutoCAD 2021, m10/review1 q3: frozen layers are told in the order they were made, whatever the order frozen in.
        [Fact]
        public void TheFrozenLayersOfAViewport_AreToldInTheOrderTheyWereMade()
        {
            ObjectId[] made = new[] { "Zz", "Aa", "Mm" }
                .Select(n => Add(Db.LayerTableId, new LayerTableRecord { Name = n }))
                .ToArray();
            ObjectId erased = Add(Db.LayerTableId, new LayerTableRecord { Name = "Gone" });
            (Transaction tr, Viewport viewport) = Shown();

            using (tr)
            {
                viewport.FreezeLayersInViewport(new[] { made[2] }.GetEnumerator());
                viewport.FreezeLayersInViewport(new[] { made[1], made[0] }.GetEnumerator());
                Assert.Equal(made, viewport.GetFrozenLayers().Cast<ObjectId>());

                // No id is eNullObjectId; what is no layer, or an erased one, is passed over.
                Get<LayerTableRecord>(tr, erased).Erase();
                viewport.FreezeLayersInViewport(new[] { erased, Db.ContinuousLinetype }.GetEnumerator());
                Refused(ErrorStatus.NullObjectId, () => viewport.FreezeLayersInViewport(Nothing()));
                Refused(ErrorStatus.NullObjectId, () => viewport.ThawLayersInViewport(Nothing()));
                Assert.Equal(made, viewport.GetFrozenLayers().Cast<ObjectId>());
            }

            static System.Collections.IEnumerator Nothing() => new[] { ObjectId.Null }.GetEnumerator();
        }

        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        // A viewport on the sheet of the first layout, in a transaction.
        private (Transaction, Viewport) Shown()
        {
            HostApplicationServices.WorkingDatabase = Db;
            LayoutManager.Current.CurrentLayout = "Layout1";
            Transaction tr = Db.TransactionManager.StartTransaction();
            var table = Get<BlockTable>(tr, Db.BlockTableId, OpenMode.ForRead);
            var sheet = Get<BlockTableRecord>(tr, table[BlockTableRecord.PaperSpace]);
            var viewport = new Viewport
            {
                CenterPoint = new Point3d(5, 4, 0),
                Width = 6,
                Height = 4,
            };
            sheet.AppendEntity(viewport);
            tr.AddNewlyCreatedDBObject(viewport, true);
            viewport.On = true;
            return (tr, viewport);
        }

        // AutoCAD 2021, m10/review1 q2: the clip entity is told while the clip is off.
        [Fact]
        public void TheClipOfAViewport_IsToldWhileItIsOff()
        {
            (Transaction tr, Viewport viewport) = Shown();

            using (tr)
            {
                var sheet = Get<BlockTableRecord>(tr, viewport.BlockId);
                var circle = new Circle(new Point3d(5, 4, 0), Vector3d.ZAxis, 2);
                ObjectId id = sheet.AppendEntity(circle);
                tr.AddNewlyCreatedDBObject(circle, true);
                viewport.NonRectClipEntityId = id;
                viewport.NonRectClipOn = false;

                Assert.False(viewport.NonRectClipOn);
                Assert.Equal(id, viewport.NonRectClipEntityId);
                Assert.Equal(viewport.ObjectId, LayoutManager.Current.GetNonRectangularViewportIdFromClipId(id));
                viewport.NonRectClipOn = true;
                Assert.Equal(id, viewport.NonRectClipEntityId);
            }
        }

        // AutoCAD 2021, m10/review1 q4: its own files of linetypes are named with no folder, acad.lin in inches and
        // acadiso.lin in millimetres. OpenCAD2D ships neither and has its own set under their names.
        [Theory]
        [InlineData("acad.lin", 0.75, 2.0)]
        [InlineData("acad", 0.75, 2.0)]
        [InlineData("acadiso.lin", 19.05, 50.8)]
        public void ALinetypeOfAutoCADsFile_IsLoaded(string file, double dashed, double center)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = Get<LinetypeTable>(tr, Db.LinetypeTableId, OpenMode.ForRead);
            double Length(string name) => Get<LinetypeTableRecord>(tr, table[name], OpenMode.ForRead).PatternLength;

            Db.LoadLineTypeFile("DASHED", file);
            Db.LoadLineTypeFile("CENTER", file);
            Db.LoadLineTypeFile("phantom*", file);

            Assert.Equal(dashed, Length("DASHED"), 9);
            Assert.Equal(center, Length("CENTER"), 9);
            Assert.True(table.Has("PHANTOM") && table.Has("PHANTOM2"));
            Refused(ErrorStatus.DuplicateRecordName, () => Db.LoadLineTypeFile("CENTER", file));
            Refused(ErrorStatus.DuplicateRecordName, () => Db.LoadLineTypeFile("PHANTOM*", file));
            Refused(ErrorStatus.UndefinedLineType, () => Db.LoadLineTypeFile("NOPE", file));
            Refused(ErrorStatus.FileSystemErr, () => Db.LoadLineTypeFile("DOT", "nothing.lin"));
        }

        // AutoCAD 2021, m10/review1 q4: a plot of the layout is not centred, and is not set either way.
        [Fact]
        public void APlotOfTheLayout_IsNotCentred()
        {
            var setup = new PlotSettings(false);
            PlotSettingsValidator validator = PlotSettingsValidator.Current;

            Refused(ErrorStatus.InvalidInput, () => validator.SetPlotCentered(setup, true));
            Refused(ErrorStatus.InvalidInput, () => validator.SetPlotCentered(setup, false));
            validator.SetPlotType(setup, DatabaseServices.PlotType.Extents);
            validator.SetPlotCentered(setup, true);
            validator.SetPlotType(setup, DatabaseServices.PlotType.Layout);
            Assert.False(setup.PlotCentered);
        }

        private string Table(ObjectId table, bool erased)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var records = Get<SymbolTable>(tr, table, OpenMode.ForRead);

            if (erased)
            {
                records = records.IncludingErased;
            }

            return string.Join(
                ",",
                records
                    .Cast<ObjectId>()
                    .Select(id =>
                        Get<SymbolTableRecord>(tr, id, OpenMode.ForRead) is var r && id.IsErased
                            ? r.Name + "~"
                            : NameOf(id)
                    )
            );
        }

        [Fact]
        public void ARecordErased_IsToldSoAfterUndoAndRedo_AndAfterAnAbort()
        {
            ObjectId id = Add(Db.LayerTableId, new LayerTableRecord { Name = "E" });

            void Erase(bool commit)
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                Get<LayerTableRecord>(tr, id).Erase();

                if (commit)
                {
                    tr.Commit();
                }
            }

            (bool, bool, bool, bool, string, string) Told()
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var layers = Get<LayerTable>(tr, Db.LayerTableId, OpenMode.ForRead);
                var all = (LayerTable)layers.IncludingErased;
                return (
                    layers.Has("E"),
                    layers.Has(id),
                    all.Has("E"),
                    id.IsErased,
                    string.Join(",", layers.Cast<ObjectId>().Select(i => i == id ? "E" : "0")),
                    string.Join(",", all.Cast<ObjectId>().Select(i => i == id ? "E" : "0"))
                );
            }

            var there = (true, true, true, false, "0,E", "0,E");
            var gone = (false, true, false, true, "0", "0,E");
            Erase(false);
            Assert.Equal(there, Told());
            Erase(true);
            Assert.Equal(gone, Told());
            Assert.True(Document.Undo());
            Assert.Equal(there, Told());
            Assert.True(Document.Redo());
            var redone = Told();
            Assert.Equal((false, false, true), (redone.Item1, redone.Item3, redone.Item4));
            Assert.True(Document.Undo());
            Assert.Equal(there, Told());
        }

        // Each change is one step: U gives the drawing from before, REDO the one after.
        [Fact]
        public void ViewportsPageSetupsLayoutsStatesAndViews_AreUndoneAndRedone()
        {
            HostApplicationServices.WorkingDatabase = Db;
            LayoutManager layouts = LayoutManager.Current;
            layouts.CurrentLayout = "Layout1";
            ObjectId layer = Add(Db.LayerTableId, new LayerTableRecord { Name = "F" });
            ObjectId viewport = ObjectId.Null;
            var wrong = new List<string>();

            void Step(string what, Action<Transaction> act)
            {
                string before = StateButTheSeed();

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    act(tr);
                    tr.Commit();
                }

                string after = StateButTheSeed();

                if (before == after)
                {
                    wrong.Add(what + " writes nothing");
                    return;
                }

                Document.Undo();

                if (StateButTheSeed() != before)
                {
                    wrong.Add(what + " is not undone");
                }

                Document.Redo();

                if (StateButTheSeed() != after)
                {
                    wrong.Add(what + " is not redone");
                }
            }

            Viewport View(Transaction tr) => Get<Viewport>(tr, viewport);
            Step("viewport", tr =>
            {
                var table = Get<BlockTable>(tr, Db.BlockTableId, OpenMode.ForRead);
                var sheet = Get<BlockTableRecord>(tr, table[BlockTableRecord.PaperSpace]);
                var made = new Viewport
                {
                    CenterPoint = new Point3d(5, 4, 0),
                    Width = 6,
                    Height = 4,
                };
                viewport = sheet.AppendEntity(made);
                tr.AddNewlyCreatedDBObject(made, true);
                made.On = true;
            });
            Step("scale and lock", tr =>
            {
                View(tr).CustomScale = 0.02;
                View(tr).Locked = true;
            });
            Step("frozen layers", tr => View(tr).FreezeLayersInViewport(new[] { layer }.GetEnumerator()));
            Step("overrides", tr =>
                Get<LayerTableRecord>(tr, layer).GetViewportOverrides(viewport).Color = Color.FromColorIndex(
                    ColorMethod.ByAci,
                    3
                )
            );
            Step("page setup added", tr =>
            {
                var setup = new PlotSettings(false) { PlotSettingsName = "S" };
                setup.AddToPlotSettingsDictionary(Db);
                tr.AddNewlyCreatedDBObject(setup, true);
            });
            Step("page setup of a layout", tr =>
            {
                var layout = Get<Layout>(tr, layouts.GetLayoutId("Layout1"));
                PlotSettingsValidator.Current.SetPlotRotation(layout, PlotRotation.Degrees090);
                PlotSettingsValidator.Current.SetPlotConfigurationName(layout, "DWG To PDF.pc3", null);
            });
            Step("layout", _ => layouts.CreateLayout("N"));
            Step("layout renamed", _ => layouts.RenameLayout("N", "M"));
            Step("layout copied", _ => layouts.CopyLayout("Layout1", "Copy"));
            Step("layout deleted", _ => layouts.DeleteLayout("M"));
            Step("layer state", _ => Db.LayerStateManager.SaveLayerState("S", LayerStateMasks.Color, ObjectId.Null));
            Step("layer state deleted", _ => Db.LayerStateManager.DeleteLayerState("S"));
            Step("view", tr =>
            {
                var view = new ViewTableRecord
                {
                    Name = "V",
                    CenterPoint = new Point2d(3, 4),
                    LensLength = 35,
                };
                Get<ViewTable>(tr, Db.ViewTableId).Add(view);
                tr.AddNewlyCreatedDBObject(view, true);
            });
            Step("view changed", tr =>
                Get<ViewTableRecord>(tr, Get<ViewTable>(tr, Db.ViewTableId)["V"]).CenterPoint = new Point2d(7, 8)
            );
            Step("group", tr =>
            {
                var group = new Group("g", true);
                Get<DBDictionary>(tr, Db.GroupDictionaryId).SetAt("G", group);
                tr.AddNewlyCreatedDBObject(group, true);
            });
            Assert.Empty(wrong);
        }

        // With no canvas, what a tool sets of the view shown is what is saved.
        [Fact]
        public void TheViewShownOfADrawingInTheBackground_IsSavedAsAToolChangedIt()
        {
            string file = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "m10-" + Guid.NewGuid().ToString("N") + ".dwg"
            );

            try
            {
                using (var side = new Database(true, true))
                {
                    using Transaction tr = side.TransactionManager.StartTransaction();
                    var active = Get<ViewportTableRecord>(tr, side.CurrentViewportTableRecordId);
                    active.Height = 500;
                    active.CenterPoint = new Point2d(70, 80);
                    tr.Commit();
                    side.SaveAs(file, DwgVersion.AC1032);
                }

                using var read = new Database(false, true);
                read.ReadDwgFile(file, FileOpenMode.OpenForReadAndReadShare, true, null);
                using Transaction after = read.TransactionManager.StartTransaction();
                var shown = Get<ViewportTableRecord>(after, read.CurrentViewportTableRecordId, OpenMode.ForRead);
                Assert.Equal(500, shown.Height, 9);
                Assert.Equal(new Point2d(70, 80), shown.CenterPoint);
            }
            finally
            {
                System.IO.File.Delete(file);
            }
        }

        // The delete of the shown layout in a transaction shows another at once and is one step of U.
        [Fact]
        public void TheShownLayoutDeletedInATransaction_IsOneStep()
        {
            HostApplicationServices.WorkingDatabase = Db;
            LayoutManager layouts = LayoutManager.Current;
            layouts.CreateLayout("K");
            layouts.CurrentLayout = "K";
            string before = Tabs(layouts);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                layouts.DeleteLayout("K");
                Assert.Equal("Layout1", layouts.CurrentLayout);
                tr.Commit();
            }

            Assert.Equal("Model Layout1 | Layout1", Tabs(layouts));
            Assert.True(Document.Undo());
            Assert.Equal(before, Tabs(layouts));
            Assert.True(Document.Redo());
            Assert.Equal("Model Layout1 | Layout1", Tabs(layouts));
        }
    }
}
