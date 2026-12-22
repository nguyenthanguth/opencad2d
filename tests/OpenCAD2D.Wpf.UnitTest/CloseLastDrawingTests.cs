using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Closing the last drawing (UI-02, UI-03): the Block Editor tab is hidden and unselected on the start screen, the
    /// Parameters Manager palette and ribbon general boxes hold no closed drawing, and caches (<see cref="CadTilesView"/>,
    /// <see cref="ToolPalettesViewModel"/>, Hatch origin picking, and named-view pick state) release the closed
    /// <see cref="CadDocument"/> so the garbage collector can collect it.
    /// </summary>
    public sealed class CloseLastDrawingTests
    {
        private static CadDocument DrawingWithBlockAndView()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var door = new DxfBlockTableRecord { Name = "DOOR_900", Origin = GeoPoint3.Origin };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), door));
            var view = new DxfViewTableRecord
            {
                Name = "PLAN_VIEW",
                CenterPoint = new GeoPoint2(50, 0),
                Height = 200,
                Width = 300,
                IsPaperspaceView = false,
            };
            database.ViewTable.Add(view);
            return CadDocument.From(database, "plan.dxf");
        }

        private static void Collect()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        [Fact]
        public void ClosingTheLastDrawingInBlockEditor_HidesTheTab_DetachesParametersPalette_AndRaisesGeneralBoxes()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            CadDocument document = DrawingWithBlockAndView();
            model.OpenDocument(document);

            model.ShowBlockEdit = dialog =>
            {
                dialog.Name = "DOOR_900";
                dialog.Close(CadDialogAction.Ok);
                return true;
            };
            model.StartCommand("BEDIT");
            Assert.True(model.IsBlockEditing);
            Assert.True(model.BlockEditorTab.IsTabVisible);
            Assert.Same(model.BlockEditorTab, model.SelectedTab);

            ParametersPaletteViewModel parameters = null;
            model.ShowParameters = (palette, show) => parameters = palette;
            model.StartCommand("PARAMETERS");
            Assert.NotNull(parameters);
            Assert.Same(document, parameters.Document);
            Assert.True(parameters.NewCommand.CanExecute(null));

            var raised = new HashSet<string>(StringComparer.Ordinal);
            model.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            Assert.True(model.CloseDocument());

            Assert.False(model.HasDocument);
            Assert.Null(model.Document);
            Assert.False(model.IsBlockEditing);
            Assert.False(model.BlockEditorTab.IsTabVisible);
            Assert.Null(model.BlockEditorTab.TabContent);
            Assert.Null(model.SelectedTab);
            Assert.True(model.IsHomeTabSelected);

            Assert.Null(parameters.Document);
            Assert.False(parameters.HasDocument);
            Assert.Empty(parameters.Rows);
            Assert.False(parameters.NewCommand.CanExecute(null));
            parameters.NewCommand.Execute(null);
            Assert.Empty(parameters.Rows);
            Assert.Empty(CadParameters.Rows(document));

            Assert.Contains(nameof(MainViewModel.CurrentColor), raised);
            Assert.Contains(nameof(MainViewModel.CurrentLinetype), raised);
            Assert.Contains(nameof(MainViewModel.CurrentLineweight), raised);
            Assert.Equal(string.Empty, model.CurrentColor);
            Assert.Equal(string.Empty, model.CurrentLinetype);
            Assert.Equal(string.Empty, model.CurrentLineweight);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference OpenBeditAndParametersThenClose(
            MainViewModel model,
            out ParametersPaletteViewModel parameters
        )
        {
            CadDocument document = DrawingWithBlockAndView();
            var weak = new WeakReference(document);
            model.OpenDocument(document);

            model.ShowBlockEdit = dialog =>
            {
                dialog.Name = "DOOR_900";
                dialog.Close(CadDialogAction.Ok);
                return true;
            };
            model.StartCommand("BEDIT");
            Assert.True(model.IsBlockEditing);

            ParametersPaletteViewModel shown = null;
            model.ShowParameters = (palette, show) => shown = palette;
            model.StartCommand("PARAMETERS");
            parameters = shown;
            Assert.NotNull(parameters);

            Assert.True(model.CloseDocument());
            return weak;
        }

        [Fact]
        public void ClosingTheLastDrawingInBlockEditorAndParameters_AllowsTheDocumentToBeCollected()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            WeakReference weak = OpenBeditAndParametersThenClose(model, out ParametersPaletteViewModel parameters);

            Collect();

            Assert.False(weak.IsAlive);
            GC.KeepAlive(model);
            GC.KeepAlive(parameters);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference RenderTilesThenClose(MainViewModel model, CadTilesView tilesView)
        {
            CadDocument document = DrawingWithBlockAndView();
            var weak = new WeakReference(document);
            model.OpenDocument(document);
            model.SetCanvasSize(800, 600);
            model.Execute("-VPORTS");
            model.Execute("2");
            model.Execute("V");
            model.ModelTiles.AreaAspect = 800.0 / 600.0;

            var target = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);
            tilesView.Refresh();
            tilesView.Measure(new Size(800, 600));
            tilesView.Arrange(new Rect(0, 0, 800, 600));
            target.Render(tilesView);
            Assert.True(tilesView.PicturesMade > 0);

            Assert.True(model.CloseDocument());
            return weak;
        }

        [Fact]
        public void CadTilesView_ReleasesTheClosedDocument_SoItCanBeCollected()
        {
            OnSta(() =>
            {
                var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
                var options = new CanvasOptions();
                var tilesView = new CadTilesView();
                tilesView.Attach(model, options);

                WeakReference weak = RenderTilesThenClose(model, tilesView);

                Collect();

                Assert.False(weak.IsAlive);
                GC.KeepAlive(model);
                GC.KeepAlive(tilesView);
                GC.KeepAlive(options);
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference DrawToolPaletteBlockPictureThenClose(
            MainViewModel model,
            ToolPalettesViewModel palettes
        )
        {
            CadDocument document = DrawingWithBlockAndView();
            var weak = new WeakReference(document);
            model.OpenDocument(document);

            ToolPaletteTabViewModel blocks = palettes.NewPalette("Blocks");
            blocks.Palette.Add(CadTool.ForBlock("DOOR_900", null, "DOOR_900"));
            palettes.Reload();
            ToolItemViewModel item = palettes.Items.Single(i => i.Name == "DOOR_900");
            Assert.NotNull(item.Picture);

            Assert.True(model.CloseDocument());

            // ToolPalettesWindow.OnMainChanged calls Model.Reload() whenever MainViewModel.Document changes.
            palettes.Reload();
            return weak;
        }

        [Fact]
        public void ToolPalettesViewModel_ReleasesTheClosedDocument_SoItCanBeCollected()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    var palettes = new ToolPalettesViewModel(model);

                    WeakReference weak = DrawToolPaletteBlockPictureThenClose(model, palettes);

                    Collect();

                    Assert.False(weak.IsAlive);
                    palettes.Detach();
                    GC.KeepAlive(model);
                    GC.KeepAlive(palettes);
                }
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference AbandonHatchOriginPickThenClose(MainViewModel model)
        {
            CadDocument document = DrawingWithBlockAndView();
            document.SupportFolders = Array.Empty<string>();
            var weak = new WeakReference(document);
            model.OpenDocument(document);

            bool picked = false;
            model.ShowHatchSettings = dialog =>
            {
                dialog.ClickToSetOrigin();
                picked = dialog.IsPickingOrigin;
                return false;
            };

            model.Execute("H");
            model.Execute("T");
            Assert.True(picked);

            Assert.True(model.CloseDocument());
            return weak;
        }

        [Fact]
        public void AbandonedHatchOriginPick_ReleasesTheClosedDocument_SoItCanBeCollected()
        {
            OnSta(() =>
            {
                var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
                WeakReference weak = AbandonHatchOriginPickThenClose(model);

                Collect();

                Assert.False(weak.IsAlive);
                GC.KeepAlive(model);
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference PickNamedViewThenClose(MainViewModel model)
        {
            CadDocument document = DrawingWithBlockAndView();
            var weak = new WeakReference(document);
            model.OpenDocument(document);
            model.SetCanvasSize(800, 600);

            Assert.Contains("PLAN_VIEW", model.NamedViewItems);
            model.SelectedNamedView = "PLAN_VIEW";
            Assert.Equal("PLAN_VIEW", model.SelectedNamedView);

            Assert.True(model.CloseDocument());
            return weak;
        }

        [Fact]
        public void PickedNamedView_ReleasesTheClosedDocument_SoItCanBeCollected()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            WeakReference weak = PickNamedViewThenClose(model);

            Collect();

            Assert.False(weak.IsAlive);
            GC.KeepAlive(model);
        }

        [Fact]
        public void ClosingTheLastDrawingWithATableCellSelected_HidesTheTableCellTab()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "tables.dxf"));
            model.ShowInsertTable = dialog =>
            {
                dialog.Columns = "3";
                dialog.ColumnWidth = "40";
                dialog.DataRows = "2";
                dialog.Ok();
                return true;
            };
            model.Execute("TABLE");
            model.Execute("0,0");
            model.Escape();
            string handle = model.Document.ModelSpace.Block.OfType<DxfTable>().Single().Handle;
            model.ShowTableCell(new TableCellViewModel(model, handle, 0, 0));
            Assert.True(model.TableCellTab.IsTabVisible);
            Assert.Same(model.TableCellTab, model.SelectedTab);

            Assert.True(model.CloseDocument());

            Assert.False(model.TableCellTab.IsTabVisible);
            Assert.Null(model.TableCellTab.TabContent);
            Assert.Null(model.TableCell);
            Assert.Null(model.SelectedTab);
        }
    }
}
