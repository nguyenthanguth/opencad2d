using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The View tab's named view box through a viewport of a layout, where it works as in model space: the model views are
    /// listed, a view picked goes into the viewport and stays named until the viewport's view is moved; and the status bar's
    /// lock of a viewport MVIEW NAmed made. No window is made.
    /// </summary>
    public sealed class NamedViewBoxInViewportTests
    {
        private static MainViewModel TwoViews()
        {
            var db = new DxfDatabase("AC1032");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(400, 360, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(db, "plan.dxf"), "plan.dxf");
            model.SetCanvasSize(400, 300);
            Run(model, "-VIEW", "W", "North", "0,0", "100,80", "-VIEW", "W", "South", "200,200", "400,360");
            return model;
        }

        private static void Run(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Execute(line);
            }

            Assert.False(model.IsCommandRunning, "Waits at: " + model.Prompt);
        }

        [Fact]
        public void AViewPickedThroughAViewport_StaysNamedUntilTheViewportsViewMoves()
        {
            MainViewModel model = TwoViews();
            Run(model, "TILEMODE", "0", "MVIEW", "10,10", "200,150");
            Assert.Equal(new[] { "Unsaved View" }, model.NamedViewItems);
            Run(model, "MSPACE");
            Assert.Equal(new[] { "Unsaved View", "North", "South" }, model.NamedViewItems);

            model.SelectedNamedView = "North";

            Assert.Equal("North", model.SelectedNamedView);
            DxfViewport viewport = model.Document.ActiveViewport;
            Assert.Equal(50.0, viewport.ViewCenter.X, 6);
            Assert.Equal(40.0, viewport.ViewCenter.Y, 6);

            Run(model, "ZOOM", "0.5X");
            Assert.Equal("Unsaved View", model.SelectedNamedView);

            model.SelectedNamedView = "North";
            Assert.Equal("North", model.SelectedNamedView);
            Run(model, "U");
            Assert.Equal("Unsaved View", model.SelectedNamedView);

            model.SelectedNamedView = "South";
            Assert.Equal("South", model.SelectedNamedView);
            Run(model, "PSPACE");
            Assert.Equal("Unsaved View", model.SelectedNamedView);
            Assert.Equal(new[] { "Unsaved View" }, model.NamedViewItems);
        }

        [Fact]
        public void AnotherViewportWorkedThrough_PutsTheBoxOnUnsavedView()
        {
            MainViewModel model = TwoViews();
            Run(model, "TILEMODE", "0", "MVIEW", "10,10", "100,100", "MVIEW", "120,10", "220,100", "MSPACE");
            model.SelectedNamedView = "North";
            Assert.Equal("North", model.SelectedNamedView);
            string first = model.Document.ActiveViewport.Handle;
            int changed = 0;
            model.PropertyChanged += (s, e) => changed += e.PropertyName == "SelectedNamedView" ? 1 : 0;

            foreach (DxfViewport other in model.Space.Layout.GetViewports())
            {
                if (other.Number != 1 && other.Handle != first)
                {
                    model.Document.WorkThrough(other.Handle, "MSPACE");
                }
            }

            Assert.NotEqual(first, model.Document.ActiveViewport.Handle);
            Assert.Equal("Unsaved View", model.SelectedNamedView);
            Assert.True(changed > 0);
        }

        [Fact]
        public void TheStatusBarsLock_IsClosedOnAViewportOfMViewNamed_AndAViewPickedThereIsRefused()
        {
            MainViewModel model = TwoViews();
            Run(model, "TILEMODE", "0", "MVIEW", "NAmed", "North", "100,100", "MSPACE");

            Assert.True(model.IsViewportLocked);

            model.SelectedNamedView = "South";

            Assert.Equal("Unsaved View", model.SelectedNamedView);
            Assert.Equal(50.0, model.Document.ActiveViewport.ViewCenter.X, 6);
        }
    }
}
