using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
