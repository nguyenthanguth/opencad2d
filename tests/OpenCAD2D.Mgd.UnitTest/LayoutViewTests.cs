using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Views, layouts, page setups, viewports and layer states as AutoCAD 2021 answered them (m10's probes p2 to p4).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LayoutViewTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private T Get<T>(Transaction tr, ObjectId id, OpenMode mode = OpenMode.ForWrite)
            where T : DBObject => (T)tr.GetObject(id, mode);

        private LayoutManager Layouts()
        {
            HostApplicationServices.WorkingDatabase = Db;
            return LayoutManager.Current;
        }

        [Fact]
        public void ANamedViewAndUcs_KeepWhatTheyAreGiven()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var views = Get<ViewTable>(tr, Db.ViewTableId);
            var view = new ViewTableRecord
            {
                Name = "V1",
                CenterPoint = new Point2d(5, 6),
                Height = 20,
                Width = 40,
                Target = new Point3d(1, 2, 3),
                LensLength = 35,
                FrontClipEnabled = true,
                FrontClipAtEye = false,
            };
            ObjectId id = views.Add(view);
            tr.AddNewlyCreatedDBObject(view, true);
            var read = Get<ViewTableRecord>(tr, id, OpenMode.ForRead);

            Assert.Equal(new Point2d(5, 6), read.CenterPoint);
            Assert.Equal(20, read.Height);
            Assert.Equal(40, read.Width);
            Assert.Equal(new Point3d(1, 2, 3), read.Target);
            Assert.Equal(35, read.LensLength);
            Assert.True(read.FrontClipEnabled);
            Assert.False(read.FrontClipAtEye);
            Assert.False(read.IsUcsAssociatedToView);
            Refused(ErrorStatus.BadUcs, () => _ = read.Ucs);

            var ucs = new UcsTableRecord
            {
                Name = "U1",
                Origin = new Point3d(1, 2, 0),
                XAxis = new Vector3d(0, 2, 0),
                YAxis = new Vector3d(-3, 0, 0),
            };
            Assert.Equal(new Vector3d(0, 1, 0), ucs.XAxis);
            ObjectId ucsId = Get<UcsTable>(tr, Db.UcsTableId).Add(ucs);
            tr.AddNewlyCreatedDBObject(ucs, true);
            view.SetUcs(ucsId);
            Assert.True(view.IsUcsAssociatedToView);
            Assert.Equal(ucsId, view.UcsName);
            Assert.Equal(new Point3d(1, 2, 0), view.Ucs.Origin);
            view.SetViewDirection(OrthographicView.LeftView);
            Assert.Equal(new Vector3d(-1, 0, 0), view.ViewDirection);
            Assert.Equal(OrthographicView.LeftView, view.ViewOrthographic);
            view.DisassociateUcsFromView();
            Assert.False(view.IsUcsAssociatedToView);
        }

        [Fact]
        public void TheEditor_GivesAndTakesTheViewOfTheCanvas()
        {
            CadCodeHost.ActiveSession = () => Session;

            try
            {
                Command(Views);
            }
            finally
            {
                CadCodeHost.ActiveSession = null;
            }
        }

        private void Views()
        {
            Session.CommandView.Resize(800, 400);
            ViewTableRecord view = Active().Editor.GetCurrentView();
            Assert.Equal(2.0, view.Width / view.Height, 9);

            view.CenterPoint = new Point2d(100, 50);
            view.Height = 40;
            view.Width = 400;
            Active().Editor.SetCurrentView(view);
            ViewTableRecord wide = Active().Editor.GetCurrentView();
            Assert.Equal(100, wide.CenterPoint.X, 9);
            Assert.Equal(400, wide.Width, 9);
            Assert.Equal(200, wide.Height, 9);
            Assert.Throws<NullReferenceException>(() => Active().Editor.SetCurrentView(null));
        }

        private ApplicationServices.Document Active() =>
            ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument;

        [Fact]
        public void Layouts_AreMadeCopiedRenamedAndDeleted_AndRefuseAsAutoCAD()
        {
            LayoutManager manager = Layouts();

            Assert.Equal(2, manager.LayoutCount);
            Assert.Equal("Model", manager.CurrentLayout);
            Assert.True(manager.LayoutExists("layout1"));
            Assert.True(manager.GetLayoutId("nope").IsNull);
            Assert.False(manager.CreateLayout("New").IsNull);
            Refused(ErrorStatus.DuplicateKey, () => manager.CreateLayout("new"));
            Refused(ErrorStatus.DuplicateKey, () => manager.CreateLayout("Model"));
            Refused(ErrorStatus.InvalidInput, () => manager.CreateLayout("a|b"));
            manager.CopyLayout("New", "Cop");
            Refused(ErrorStatus.CopyNameExists, () => manager.CopyLayout("New", "Cop"));
            Refused(ErrorStatus.CopyDoesNotExist, () => manager.CopyLayout("nope", "C2"));
            Refused(ErrorStatus.CopyIsModelSpace, () => manager.CopyLayout("Model", "C2"));
            Refused(ErrorStatus.RenameDoesNotExist, () => manager.RenameLayout("nope", "x"));
            Refused(ErrorStatus.RenameLayoutAlreadyExists, () => manager.RenameLayout("Cop", "New"));
            Refused(ErrorStatus.RenameIsModelSpace, () => manager.RenameLayout("Model", "x"));
            manager.RenameLayout("Cop", "Ren");
            manager.RenameLayout("Ren", "REN");
            manager.CurrentLayout = "New";
            Assert.Equal("New", manager.CurrentLayout);
            Assert.False(Db.TileMode);
            Refused(ErrorStatus.SetFailed, () => manager.CurrentLayout = "nope");
            manager.DeleteLayout("REN");
            Refused(ErrorStatus.DelDoesNotExist, () => manager.DeleteLayout("REN"));
            Refused(ErrorStatus.DelIsModelSpace, () => manager.DeleteLayout("Model"));
            manager.DeleteLayout("New");
            Assert.NotEqual("New", manager.CurrentLayout);
            manager.DeleteLayout("Layout1");

            // The last sheet deleted leaves a new one.
            Assert.Equal(2, manager.LayoutCount);
        }

        [Fact]
        public void APageSetupInNoDrawing_IsSetAndCopiedIntoALayout()
        {
            LayoutManager manager = Layouts();
            PlotSettingsValidator validator = PlotSettingsValidator.Current;
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var layout = Get<Layout>(tr, manager.GetLayoutId("Layout1"));
            var setup = new PlotSettings(layout.ModelType);
            setup.CopyFrom(layout);

            validator.SetPlotConfigurationName(setup, "DWG To PDF.pc3", null);
            Assert.Equal("ANSI_A_(11.00_x_8.50_Inches)", setup.CanonicalMediaName);
            validator.SetCanonicalMediaName(setup, "ISO_A4_(210.00_x_297.00_MM)");
            Assert.Equal(new Point2d(210, 297), setup.PlotPaperSize);
            Assert.Equal(new Point2d(5, 17), setup.PlotPaperMargins.MinPoint);
            validator.SetStdScaleType(setup, StdScaleType.StdScale1To50);
            Assert.Equal(0.02, setup.StdScale, 12);
            Assert.Equal(50, setup.CustomPrintScale.Denominator, 9);
            validator.SetStdScale(setup, 0.25);
            Assert.Equal(StdScaleType.StdScale1To4, setup.StdScaleType);
            validator.SetCustomPrintScale(setup, new CustomScale(2, 5));
            Assert.False(setup.UseStandardScale);
            Refused(ErrorStatus.InvalidInput, () => validator.SetCustomPrintScale(setup, new CustomScale(0, 5)));
            Refused(ErrorStatus.InvalidInput, () => validator.SetStdScaleType(setup, StdScaleType.StdScale1To5));
            Refused(ErrorStatus.InvalidInput, () => validator.SetCanonicalMediaName(setup, "nope"));
            Refused(ErrorStatus.InvalidInput, () => validator.SetPlotType(setup, PlotType.View));
            validator.SetPlotType(setup, PlotType.Extents);
            validator.SetCurrentStyleSheet(setup, "monochrome.ctb");

            layout.CopyFrom(setup);
            Assert.Equal("Layout1", layout.LayoutName);
            Assert.Equal("ISO_A4_(210.00_x_297.00_MM)", layout.CanonicalMediaName);
            Assert.Equal(PlotType.Extents, layout.PlotType);
            Assert.Equal("monochrome.ctb", layout.CurrentStyleSheet);

            setup.PlotSettingsName = "Setup1";
            setup.AddToPlotSettingsDictionary(Db);
            tr.AddNewlyCreatedDBObject(setup, true);
            Assert.True(Get<DBDictionary>(tr, Db.PlotSettingsDictionaryId).Contains("Setup1"));
        }

        [Fact]
        public void AViewport_TakesItsScaleAndFrozenLayers()
        {
            LayoutManager manager = Layouts();
            manager.CurrentLayout = "Layout1";
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = Get<LayerTable>(tr, Db.LayerTableId);
            var layer = new LayerTableRecord { Name = "F1" };
            ObjectId layerId = table.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            var space = Get<BlockTableRecord>(tr, SymbolUtilityServices.GetBlockPaperSpaceId(Db));
            var viewport = new Viewport
            {
                CenterPoint = new Point3d(5, 4, 0),
                Width = 6,
                Height = 4,
            };
            Refused(ErrorStatus.NotInDatabase, () => viewport.On = true);
            Assert.Equal(-1, viewport.Number);
            ObjectId id = space.AppendEntity(viewport);
            tr.AddNewlyCreatedDBObject(viewport, true);
            viewport.On = true;

            viewport.StandardScale = StandardScaleType.Scale1To2;
            Assert.Equal(8, viewport.ViewHeight, 9);
            viewport.CustomScale = 0.02;
            Assert.Equal(StandardScaleType.Scale1To50, viewport.StandardScale);
            Assert.Equal(200, viewport.ViewHeight, 9);
            viewport.ViewHeight = 100;
            Assert.Equal(0.04, viewport.CustomScale, 12);
            Refused(ErrorStatus.InvalidInput, () => viewport.ViewHeight = 0);
            Refused(ErrorStatus.InvalidInput, () => viewport.CustomScale = -1);
            Refused(ErrorStatus.InvalidInput, () => viewport.Width = 0);
            Refused(ErrorStatus.InvalidInput, () => viewport.StandardScale = StandardScaleType.CustomScale);

            viewport.FreezeLayersInViewport(new[] { layerId }.GetEnumerator());
            Assert.True(viewport.IsLayerFrozenInViewport(layerId));
            Assert.Equal(layerId, viewport.GetFrozenLayers()[0]);
            viewport.ThawAllLayersInViewport();
            Assert.Empty(viewport.GetFrozenLayers().Cast<ObjectId>());

            // Nothing is in model space: ScaleToFit and a scale of nought fit the limits.
            viewport.StandardScale = StandardScaleType.ScaleToFit;
            viewport.CustomScale = 0;
            Assert.True(viewport.ViewHeight > 0);

            var circle = new Circle(new Point3d(5, 4, 0), Vector3d.ZAxis, 2);
            ObjectId clip = space.AppendEntity(circle);
            tr.AddNewlyCreatedDBObject(circle, true);
            viewport.NonRectClipEntityId = clip;
            viewport.NonRectClipOn = true;
            Assert.Equal(6, viewport.Width, 9);
            Assert.Equal(4, viewport.Height, 9);
            Assert.Equal(clip, viewport.NonRectClipEntityId);
            viewport.NonRectClipEntityId = ObjectId.Null;

            LayerViewportProperties own = layer.GetViewportOverrides(id);
            Assert.False(own.IsColorOverridden);
            Assert.Equal(layer.Transparency, own.Transparency);
            own.Color = Colors.Color.FromColorIndex(Colors.ColorMethod.ByAci, 3);
            Assert.True(own.IsColorOverridden);
            Assert.True(layer.HasViewportOverrides(id));
            own.LineWeight = LineWeight.LineWeight050;
            own.IsLineWeightOverridden = false;
            Assert.False(own.IsLineWeightOverridden);
            own.RemoveOverrides();
            Assert.False(layer.HasOverrides);
        }

        [Fact]
        public void LayerStates_AreSavedPutBackRenamedAndDeleted()
        {
            LayerStateManager states = Db.LayerStateManager;
            ObjectId layer;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var table = Get<LayerTable>(tr, Db.LayerTableId);
                var made = new LayerTableRecord { Name = "F1" };
                layer = table.Add(made);
                tr.AddNewlyCreatedDBObject(made, true);
                tr.Commit();
            }

            Assert.False(states.HasLayerState("S1"));
            Assert.True(states.LayerStatesDictionaryId(false).IsNull);
            states.SaveLayerState("S1", LayerStateMasks.On | LayerStateMasks.Color, ObjectId.Null);
            Refused(ErrorStatus.DuplicateKey, () => states.SaveLayerState("S1", LayerStateMasks.On, ObjectId.Null));
            Refused(ErrorStatus.InvalidKey, () => states.SaveLayerState("a<b", LayerStateMasks.On, ObjectId.Null));
            Assert.Equal(LayerStateMasks.On | LayerStateMasks.Color, states.GetLayerStateMask("S1"));
            Refused(ErrorStatus.KeyNotFound, () => states.GetLayerStateMask("no"));
            states.SetLayerStateDescription("S1", "d");
            Assert.Equal("d", states.GetLayerStateDescription("S1"));
            Assert.True(states.CompareLayerStateToDb("S1", ObjectId.Null));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Get<LayerTableRecord>(tr, layer).IsOff = true;
                tr.Commit();
            }

            Assert.False(states.CompareLayerStateToDb("S1", ObjectId.Null));
            states.RestoreLayerState("S1", ObjectId.Null, 0, LayerStateMasks.None);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.True(Get<LayerTableRecord>(tr, layer, OpenMode.ForRead).IsOff);
            }

            states.RestoreLayerState("S1", ObjectId.Null, 0, LayerStateMasks.On);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.False(Get<LayerTableRecord>(tr, layer, OpenMode.ForRead).IsOff);
            }

            Assert.Equal("S1", states.LastRestoredLayerState);
            string file = Path.Combine(Path.GetTempPath(), "m10-" + Guid.NewGuid().ToString("N") + ".las");

            try
            {
                states.ExportLayerState("S1", file);
                states.RenameLayerState("S1", "S2");
                states.DeleteLayerState("S2");
                Assert.False(states.HasLayerState("S2"));
                Refused(ErrorStatus.KeyNotFound, () => states.DeleteLayerState("S2"));
                states.ImportLayerState(file);
                Assert.True(states.HasLayerState("S1"));
            }
            finally
            {
                System.IO.File.Delete(file);
            }
        }

        private void WriteViewsAndGroups(Transaction tr)
        {
            var views = Get<ViewTable>(tr, Db.ViewTableId);
            var view = new ViewTableRecord
            {
                Name = "V1",
                CenterPoint = new Point2d(5, 6),
                Height = 20,
            };
            views.Add(view);
            tr.AddNewlyCreatedDBObject(view, true);
            view.LensLength = 35;
            var group = new Group();
            Get<DBDictionary>(tr, Db.GroupDictionaryId).SetAt("G", group);
            tr.AddNewlyCreatedDBObject(group, true);
            Db.LayerStateManager.SaveLayerState("S", LayerStateMasks.On, ObjectId.Null);
        }

        [Fact]
        public void ViewsGroupsAndStates_AreTakenBackByAbort_AndByUndo()
        {
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                WriteViewsAndGroups(tr);
            }

            Assert.False(Db.LayerStateManager.HasLayerState("S"));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.False(Get<ViewTable>(tr, Db.ViewTableId).Has("V1"));
                Assert.False(Get<DBDictionary>(tr, Db.GroupDictionaryId).Contains("G"));
                WriteViewsAndGroups(tr);
                tr.Commit();
            }

            Assert.True(Document.Undo());
            Assert.False(Db.LayerStateManager.HasLayerState("S"));
            Assert.False(Document.Database.ViewTable.Has("V1"));
            Assert.True(Document.Redo());
            Assert.True(Db.LayerStateManager.HasLayerState("S"));
            Assert.Equal(35, ViewLens());
            Assert.NotEqual(before, StateButTheSeed());
        }

        private double ViewLens()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId id = Get<ViewTable>(tr, Db.ViewTableId)["V1"];
            return Get<ViewTableRecord>(tr, id, OpenMode.ForRead).LensLength;
        }

        [Fact]
        public void ALayoutMadeInATransaction_GoesWithItsAbort_AndItsUndo()
        {
            LayoutManager manager = Layouts();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                manager.CreateLayout("Gone");
            }

            Assert.False(manager.LayoutExists("Gone"));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                manager.CreateLayout("Kept");
                manager.CurrentLayout = "Kept";
                manager.RenameLayout("Kept", "Named");
                tr.Commit();
            }

            Assert.Equal("Named", manager.CurrentLayout);

            while (Document.Undo()) { }

            Assert.False(manager.LayoutExists("Named"));
            Assert.Equal("Model", manager.CurrentLayout);
        }
    }
}
