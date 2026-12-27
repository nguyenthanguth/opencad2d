using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The Selection list of cycling highlights the object of the row under the cursor; TRANSPARENCYDISPLAY in the window.</summary>
    public sealed class SelectionCyclingHighlightAndTransparencyTests
    {
        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    work();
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

        private static MainViewModel Drawing()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(db, "cycle.dxf"));
            return model;
        }

        [Fact]
        public void TheRowUnderTheCursorHighlightsItsObject_AndClosingTheListTakesItAway()
        {
            OnSta(() =>
            {
                MainViewModel model = Drawing();
                List<string> handles = model.Document.ModelSpace.Block.OfType<DxfLine>().Select(l => l.Handle).ToList();
                var canvas = new CadCanvas { Document = model.Document };
                ContextMenu menu = canvas.BuildCycleMenu(
                    model.Document,
                    handles,
                    false,
                    new Point(400, 300),
                    new Rect(0, 0, 1920, 1040)
                );
                List<MenuItem> rows = menu
                    .Items.OfType<MenuItem>()
                    .Where(i => i.Tag as string != "CycleListTitleBar")
                    .ToList();

                rows[1].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                Assert.Equal(handles[1], canvas.Options.Hover);

                rows[0].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                Assert.Equal(handles[0], canvas.Options.Hover);

                menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
                Assert.Null(canvas.Options.Hover);
            });
        }

        [Fact]
        public void ARowOfALockedLayerOrABlockIsHighlighted_AndAnObjectErasedMeanwhileLeavesNothingBehind()
        {
            OnSta(() =>
            {
                MainViewModel model = Drawing();
                DxfDatabase db = model.Document.Database;
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked", IsLocked = true });
                var block = new DxfBlockTableRecord { Name = "BLK" };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)));
                var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                db.ModelSpace.AppendEntity(reference);
                DxfLine locked = model.Document.ModelSpace.Block.OfType<DxfLine>().First();
                locked.Layer = "Locked";
                model.Document.Regen();
                var canvas = new CadCanvas { Document = model.Document };
                ContextMenu menu = canvas.BuildCycleMenu(
                    model.Document,
                    new[] { locked.Handle, reference.Handle },
                    false,
                    new Point(400, 300),
                    new Rect(0, 0, 1920, 1040)
                );
                List<MenuItem> rows = menu
                    .Items.OfType<MenuItem>()
                    .Where(i => i.Tag as string != "CycleListTitleBar")
                    .ToList();

                foreach (
                    (MenuItem row, string handle) in new[] { (rows[0], locked.Handle), (rows[1], reference.Handle) }
                )
                {
                    row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                    Assert.Equal(handle, canvas.Options.Hover);
                }

                model.Document.Selection.Set(new[] { reference.Handle });
                model.Execute("ERASE");
                model.Execute(string.Empty);
                rows[1].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));

                Assert.Null(canvas.Options.Hover);
                Assert.Empty(canvas.Options.Preview);
            });
        }

        [Fact]
        public void ADrawingOpenedInTheBackgroundIsNotDrawnAgainForItsTransparency()
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                OnSta(() =>
                {
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                    object prepared = null;
                    var model = new MainViewModel
                    {
                        PrepareOpeningDisplay = (document, space, progress, stop) =>
                        {
                            document.PrepareDisplay(space, progress, stop);
                            prepared = document.GetDisplay(space);
                        },
                    };

                    Task<bool> opening = model.OpenAsync(room);

                    while (!opening.IsCompleted)
                    {
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                        Thread.Sleep(5);
                    }

                    Assert.True(model.Document.TransparencyDisplay);
                    Assert.Same(prepared, model.Document.GetDisplay(model.Document.CurrentSpace));
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                });
            }
        }

        [Fact]
        public void TransparencyDisplayIs1AsAutoCadAndEveryOpenDrawingFollowsIt()
        {
            MainViewModel model = Drawing();
            StatusToggleViewModel toggle = model.Toggles.Single(t => t.Name == "TPY");

            Assert.True(toggle.IsOn);
            Assert.True(model.Document.TransparencyDisplay);
            Assert.Equal(1, Convert.ToInt32(model.Session.Editor.GetVariable("TRANSPARENCYDISPLAY")));

            model.Session.Editor.SetVariable("TRANSPARENCYDISPLAY", 0);

            Assert.False(toggle.IsOn);
            Assert.False(model.Document.TransparencyDisplay);
            Assert.False(model.Settings.TransparencyDisplay);
            Assert.False(model.Document.IsModified);

            toggle.IsOn = true;

            Assert.True(model.Document.TransparencyDisplay);
            Assert.True(model.Settings.TransparencyDisplay);
        }
    }
}
